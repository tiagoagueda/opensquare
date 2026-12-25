using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>One bore's opening in an entrance.</summary>
    public struct EntranceOpening
    {
        /// <summary>Its middle, to the right of the entrance's, and its running surface above the entrance's.</summary>
        public float X, Y;
        public BoreOutline Outline;
        public float Lining;

        /// <summary>How far behind the entrance's plane this bore begins: beside another that comes out a little further.</summary>
        public float Set;

        /// <summary>A second deck in it: its underside and surface, above the bore's running surface; 0 for none.</summary>
        public float DeckUnder, DeckTop;

        public readonly float TopAt(float x) => Y + Outline.TopAt(x - X);
        public readonly float BottomAt(float x) => Y + Outline.BottomAt(x - X);
        public readonly float Left => X - Outline.HalfWidth;
        public readonly float Right => X + Outline.HalfWidth;
        public readonly float Crown => Y + Outline.Roof;
    }

    /// <summary>
    /// An entrance to build: one or more bores coming out side by side. In its own frame: x to the right of someone
    /// going in, y above the running surface at the mouth, z into the ground, the mouth at z = 0.
    /// </summary>
    public sealed class EntranceSite
    {
        public TunnelPortalKind Kind;

        /// <summary>Left to right.</summary>
        public readonly List<EntranceOpening> Openings = new List<EntranceOpening>();

        /// <summary>Metres of hood before the mouth.</summary>
        public float Hood;

        /// <summary>Half the width kept clear before the mouth: the road or tracks as they come in.</summary>
        public float ClearHalf;

        /// <summary>Height of the ground at (x, z) in the entrance's frame.</summary>
        public Func<float, float, float> Ground = (x, z) => 0f;
    }

    /// <summary>A stretch of bore cut out of the ground, in the entrance's frame: an opening from one z to another.</summary>
    public struct EntranceCut
    {
        public EntranceOpening Opening;
        public float From, To;
    }

    /// <summary>
    /// The models of tunnel entrances (#1679), one for each <see cref="TunnelPortalKind"/>, built from the bores'
    /// outlines so any shape of bore fits. True scale; Unity-free.
    /// </summary>
    public static class TunnelEntrances
    {
        public const float WallThickness = 1f, Parapet = 1f;

        /// <summary>How far a sloped entrance's lining runs out at its foot, metres for a metre of its height.</summary>
        public const float SlopedRun = 1.2f;

        /// <summary>A wing or side wall's thickness, and how far beyond the bores the earth lies flat over them.</summary>
        const float WingThickness = 0.8f, EarthShoulder = 1.5f;

        /// <summary>Metres a cliff face leans back for a metre of its height.</summary>
        const float CliffRun = 0.15f;

        const float Bottom = -0.8f;
        const int Arc = 14;

        /// <summary>Width of a hood against its bore's: 1.4 times the area, as the Shinkansen's hoods have.</summary>
        public const float HoodWider = 1.18f;

        public static void Build(EntranceSite site, TunnelMesh mesh)
        {
            if (site.Openings.Count == 0) return;
            float half = Half(site), crown = Crown(site);
            float behind = Math.Max(site.Ground(0f, 6f), Math.Max(site.Ground(-half, 6f), site.Ground(half, 6f)));
            float top = Math.Max(crown + Parapet, Math.Min(behind + 0.5f, crown + 6f));
            switch (site.Kind)
            {
                case TunnelPortalKind.Sloped:
                    foreach (EntranceOpening o in site.Openings)
                    {
                        float run = SlopeRun(o);
                        Tube(mesh, TunnelPart.Concrete, o, o.Outline, o.Lining, y => -Math.Max(0f, o.Outline.Roof - y) * SlopedRun, 8f);
                        // A low kerb on each side where the lining's foot runs out.
                        Side(mesh, site, o.X - o.Outline.HalfWidth - o.Lining - 0.3f, 0.3f, -run - 1f, -run * 0.6f, z => 0.4f, TunnelPart.Concrete);
                        Side(mesh, site, o.X + o.Outline.HalfWidth + o.Lining, 0.3f, -run - 1f, -run * 0.6f, z => 0.4f, TunnelPart.Concrete);
                    }

                    break;

                case TunnelPortalKind.CliffFace:
                    foreach (EntranceOpening o in site.Openings) Tube(mesh, TunnelPart.Concrete, o, o.Outline, Math.Max(o.Lining, 0.5f), y => -2f, 10f);
                    break;

                case TunnelPortalKind.OpenBox:
                    Wall(mesh, site, TunnelPart.Concrete, half, crown + 0.8f, WallThickness);
                    // The roof slab's edge stands out over the mouth, with a railing on it.
                    mesh.Box(TunnelPart.Concrete, new Vector3(-half, crown + 0.1f, -0.6f), new Vector3(half, crown + 0.8f, 0f), under: true);
                    Railing(mesh, half, crown + 0.8f, -0.45f);
                    SideWalls(mesh, site, half, 14f, crown + 0.8f, TunnelPart.Concrete);
                    break;

                case TunnelPortalKind.StreetRamp:
                    Wall(mesh, site, TunnelPart.Concrete, half, crown + 0.5f, 0.6f);
                    Railing(mesh, half, crown + 0.5f, 0.3f);
                    SideWalls(mesh, site, half, 45f, crown + 0.5f, TunnelPart.Concrete);
                    break;

                case TunnelPortalKind.DaylightScreens:
                    Wall(mesh, site, TunnelPart.Concrete, WallHalf(site, half, top), top, WallThickness);
                    Screens(mesh, half, crown);
                    break;

                case TunnelPortalKind.Hood:
                case TunnelPortalKind.VentedHood:
                    Hoods(mesh, site, half, top);
                    break;

                case TunnelPortalKind.Arch:
                {
                    float wall = WallHalf(site, half, top);
                    Wall(mesh, site, TunnelPart.Stone, wall, top, WallThickness);
                    foreach (EntranceOpening o in site.Openings) Tube(mesh, TunnelPart.Stone, o, o.Outline, 0.6f, y => -0.25f, 0.1f);
                    // The coping.
                    mesh.Box(TunnelPart.Stone, new Vector3(-wall - 0.2f, top, -0.3f), new Vector3(wall + 0.2f, top + 0.3f, WallThickness + 0.2f), under: true);
                    break;
                }

                case TunnelPortalKind.TubeCollar:
                    Wall(mesh, site, TunnelPart.Concrete, WallHalf(site, half, top), top, WallThickness);
                    foreach (EntranceOpening o in site.Openings)
                    {
                        Tube(mesh, TunnelPart.Concrete, o, o.Outline, o.Lining, y => -3f, 0.1f);
                        Tube(mesh, TunnelPart.Steel, o, o.Outline.Grown(o.Lining), 0.25f, y => -0.8f, 0.1f);   // the seal's flange
                    }

                    break;

                default:
                    Wall(mesh, site, TunnelPart.Concrete, WallHalf(site, half, top), top, WallThickness);
                    Wings(mesh, site, Math.Max(half, site.ClearHalf + 0.3f), top);
                    break;
            }

            foreach (EntranceOpening o in site.Openings)
            {
                // Where the ground over a mouth is thin, the lining's outside shows until the earth closes over it.
                Tube(mesh, TunnelPart.Concrete, o, o.Outline, o.Lining, y => 0.5f, 12f + o.Set, outsideOnly: true);
                if (o.Set > 0.02f) Sleeve(mesh, o);
                if (o.DeckTop > o.DeckUnder && o.DeckUnder > 0f)
                {
                    // The upper deck's edge.
                    float w = o.Outline.HalfWidthAt(o.DeckTop);
                    mesh.Quad(TunnelPart.Concrete, new Vector3(o.X - w, o.Y + o.DeckUnder, 0.02f), new Vector3(o.X + w, o.Y + o.DeckUnder, 0.02f),
                        new Vector3(o.X + w, o.Y + o.DeckTop, 0.02f), new Vector3(o.X - w, o.Y + o.DeckTop, 0.02f), -Vector3.UnitZ);
                }
            }

            Earth(mesh, site, half, crown);
        }

        /// <summary>Half the width of all the bores with their linings, from the entrance's middle.</summary>
        public static float Half(EntranceSite site)
        {
            float half = 0f;
            foreach (EntranceOpening o in site.Openings) half = Math.Max(half, Math.Abs(o.X) + o.Outline.HalfWidth + o.Lining);
            return half;
        }

        public static float Crown(EntranceSite site)
        {
            float crown = float.NegativeInfinity;
            foreach (EntranceOpening o in site.Openings) crown = Math.Max(crown, o.Crown + o.Lining);
            return crown;
        }

        static float SlopeRun(in EntranceOpening o) => Math.Max(0f, o.Outline.Roof) * SlopedRun;

        /// <summary>The ground is cut from this far above the running surface up; the shader has the same figure (TunnelHoles.hlsl).</summary>
        public const float CutFloor = 0.03f;

        /// <summary>
        /// What the ground must be cut away in, so nothing of it stands in the mouth and nothing beside it is missing:
        /// each bore's own outline, a little into its lining, from just before the mouth to where the ground is well over the crown.
        /// Only above the running surface (<see cref="CutFloor"/>): the ground beside the road before the mouth stays.
        /// </summary>
        public static List<EntranceCut> Cuts(EntranceSite site)
        {
            var cuts = new List<EntranceCut>();
            foreach (EntranceOpening o in site.Openings)
            {
                float into = o.Lining * 0.5f, to = 4f;
                while (to < 80f && !Covered(site, o, to)) to += 2f;
                EntranceOpening grown = o;
                grown.Outline = o.Outline.Grown(into);
                // Before the mouth only under what stands out of it: ground cut open beside a road would show nothing behind it.
                float from = site.Kind switch
                {
                    TunnelPortalKind.Sloped => -SlopeRun(o),
                    TunnelPortalKind.CliffFace => -2f,
                    TunnelPortalKind.TubeCollar => -3f,
                    TunnelPortalKind.Hood or TunnelPortalKind.VentedHood => -Math.Max(5f, site.Hood),
                    _ => -0.2f,
                };
                cuts.Add(new EntranceCut { Opening = grown, From = from, To = to + 4f });
            }

            return cuts;
        }

        static bool Covered(EntranceSite site, in EntranceOpening o, float z)
        {
            float crown = o.Crown + o.Lining + 0.3f, side = o.Outline.HalfWidth;
            for (int i = 0; i < 3; i++)
            {
                if (site.Ground(o.X, z + i * 2f) < crown || site.Ground(o.X - side, z + i * 2f) < crown || site.Ground(o.X + side, z + i * 2f) < crown) return false;
            }

            return true;
        }

        // ---- Parts ------------------------------------------------------------------

        /// <summary>A wall across the mouth with the bores' openings left out, whatever their outlines.</summary>
        static void Wall(TunnelMesh mesh, EntranceSite site, TunnelPart part, float half, float top, float thick)
        {
            Face(mesh, part, site.Openings, -half, half, Bottom, top, 0f, -Vector3.UnitZ);
            Face(mesh, part, site.Openings, -half, half, Bottom, top, thick, Vector3.UnitZ);
            mesh.Quad(part, new Vector3(-half, top, 0f), new Vector3(half, top, 0f), new Vector3(half, top, thick), new Vector3(-half, top, thick), Vector3.UnitY);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = half * side;
                mesh.Quad(part, new Vector3(x, Bottom, 0f), new Vector3(x, Bottom, thick), new Vector3(x, top, thick), new Vector3(x, top, 0f), Vector3.UnitX * side);
            }
        }

        /// <summary>An upright face at <paramref name="z"/>, in strips: over and under each opening, and whole between them.</summary>
        public static void Face(TunnelMesh mesh, TunnelPart part, IReadOnlyList<EntranceOpening> openings, float left, float right, float bottom, float top, float z, Vector3 normal)
        {
            var xs = new List<float> { left, right };
            foreach (EntranceOpening o in openings)
            {
                for (int i = 0; i <= Arc; i++) xs.Add(o.X - o.Outline.HalfWidth * (float)Math.Cos(Math.PI * i / Arc));
            }

            xs.RemoveAll(x => x < left || x > right);
            xs.Sort();
            for (int i = 1; i < xs.Count; i++)
            {
                float a = xs[i - 1], b = xs[i], mid = (a + b) * 0.5f;
                if (b - a < 1e-4f) continue;
                int within = -1;
                for (int k = 0; k < openings.Count; k++)
                {
                    if (mid > openings[k].Left && mid < openings[k].Right) within = k;
                }

                if (within < 0)
                {
                    mesh.Quad(part, new Vector3(a, bottom, z), new Vector3(b, bottom, z), new Vector3(b, top, z), new Vector3(a, top, z), normal);
                    continue;
                }

                EntranceOpening o = openings[within];
                float ta = Math.Min(top, o.TopAt(a)), tb = Math.Min(top, o.TopAt(b)), fa = Math.Max(bottom, o.BottomAt(a)), fb = Math.Max(bottom, o.BottomAt(b));
                mesh.Quad(part, new Vector3(a, ta, z), new Vector3(b, tb, z), new Vector3(b, top, z), new Vector3(a, top, z), normal);
                mesh.Quad(part, new Vector3(a, bottom, z), new Vector3(b, bottom, z), new Vector3(b, fb, z), new Vector3(a, fa, z), normal);
            }
        }

        /// <summary>
        /// A tube round an outline from <paramref name="front"/> (z by height above the running surface) back to
        /// <paramref name="back"/>: outside, inside up to the mouth, and the rim between them.
        /// </summary>
        static void Tube(TunnelMesh mesh, TunnelPart part, EntranceOpening o, BoreOutline inner, float thick, Func<float, float> front, float back, bool outsideOnly = false)
        {
            List<Vector2> a = inner.Ring(Arc), b = inner.Grown(thick).Ring(Arc);
            for (int i = 0; i < a.Count; i++)
            {
                int j = (i + 1) % a.Count;
                Vector2 a0 = a[i], a1 = a[j], b0 = b[i], b1 = b[j];
                Vector2 edge = b1 - b0;
                if (edge.LengthSquared() < 1e-8f) continue;
                Vector2 n2 = Vector2.Normalize(new Vector2(edge.Y, -edge.X));   // outwards of a counter-clockwise ring
                var n = new Vector3(n2.X, n2.Y, 0f);
                Vector3 P(Vector2 p, float z) => new Vector3(o.X + p.X, o.Y + p.Y, z);
                float f0 = front(a0.Y), f1 = front(a1.Y);
                mesh.Quad(part, P(b0, f0), P(b1, f1), P(b1, back), P(b0, back), n);
                if (outsideOnly) continue;
                if (f0 < 0f || f1 < 0f) mesh.Quad(part, P(a0, f0), P(a1, f1), P(a1, 0f), P(a0, 0f), -n);
                Vector3 rim = Vector3.Cross(P(a1, f1) - P(a0, f0), P(b0, f0) - P(a0, f0));
                if (rim.LengthSquared() < 1e-10f) continue;
                rim = Vector3.Normalize(rim);
                mesh.Quad(part, P(a0, f0), P(a1, f1), P(b1, f1), P(b0, f0), rim.Z > 0f ? -rim : rim);
            }
        }

        /// <summary>The bore's inner skin from the entrance's plane to where the bore itself begins.</summary>
        static void Sleeve(TunnelMesh mesh, EntranceOpening o)
        {
            List<Vector2> ring = o.Outline.Ring(Arc);
            for (int i = 0; i < ring.Count; i++)
            {
                Vector2 p = ring[i], q = ring[(i + 1) % ring.Count], edge = q - p;
                if (edge.LengthSquared() < 1e-8f) continue;
                Vector2 n = Vector2.Normalize(new Vector2(-edge.Y, edge.X));
                mesh.Quad(TunnelPart.Concrete, new Vector3(o.X + p.X, o.Y + p.Y, 0f), new Vector3(o.X + q.X, o.Y + q.Y, 0f),
                    new Vector3(o.X + q.X, o.Y + q.Y, o.Set), new Vector3(o.X + p.X, o.Y + p.Y, o.Set), new Vector3(n.X, n.Y, 0f));
            }
        }

        /// <summary>How far a headwall runs to each side: until the cutting's slope before it is as high as it is.</summary>
        static float WallHalf(EntranceSite site, float half, float top)
        {
            float wall = Math.Max(half + 1f, site.ClearHalf + 1f);
            while (wall < half + 14f && Math.Min(site.Ground(-wall, -0.5f), site.Ground(wall, -0.5f)) < top - 0.5f
                && Math.Max(site.Ground(-wall, 4f), site.Ground(wall, 4f)) > 1f) wall += 1f;
            return wall;
        }

        /// <summary>A wall along the approach, <paramref name="x"/> its left face, from z <paramref name="from"/> to <paramref name="to"/>, its top given along it.</summary>
        static void Side(TunnelMesh mesh, EntranceSite site, float x, float thick, float from, float to, Func<float, float> top, TunnelPart part)
        {
            const float Step = 3f;
            int n = Math.Max(1, (int)Math.Ceiling((to - from) / Step));
            for (int i = 0; i < n; i++)
            {
                float z0 = from + (to - from) * i / n, z1 = from + (to - from) * (i + 1) / n, t0 = top(z0), t1 = top(z1);
                Vector3 P(float px, float y, float z) => new Vector3(px, y, z);
                float x1 = x + thick;
                mesh.Quad(part, P(x, Bottom, z0), P(x, Bottom, z1), P(x, t1, z1), P(x, t0, z0), -Vector3.UnitX);
                mesh.Quad(part, P(x1, Bottom, z0), P(x1, Bottom, z1), P(x1, t1, z1), P(x1, t0, z0), Vector3.UnitX);
                Vector3 up = Vector3.Normalize(new Vector3(0f, z1 - z0, t0 - t1));
                mesh.Quad(part, P(x, t0, z0), P(x1, t0, z0), P(x1, t1, z1), P(x, t1, z1), up);
                if (i == 0) mesh.Quad(part, P(x, Bottom, z0), P(x1, Bottom, z0), P(x1, t0, z0), P(x, t0, z0), -Vector3.UnitZ);
            }
        }

        /// <summary>Wing walls falling from the headwall's top to the foot of the cutting.</summary>
        static void Wings(TunnelMesh mesh, EntranceSite site, float half, float top)
        {
            float run = Math.Min(15f, Math.Max(4f, top * 1.5f));
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side < 0 ? -half - WingThickness : half;
                Side(mesh, site, x, WingThickness, -run, 0f, z => 0.6f + (top - 0.6f) * (1f + z / run), TunnelPart.Concrete);
            }
        }

        /// <summary>Walls along a ramp, a metre over the ground beside them, never over the entrance's roof.</summary>
        static void SideWalls(TunnelMesh mesh, EntranceSite site, float half, float longest, float roof, TunnelPart part)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side < 0 ? -Math.Max(half, site.ClearHalf + 0.3f) : Math.Max(half, site.ClearHalf + 0.3f);
                float beside = x + side * 6f, run = 4f;
                while (run < longest && site.Ground(beside, -run) > 0.6f - run * 0.1f) run += 2f;
                Side(mesh, site, side < 0 ? x - 0.5f : x, 0.5f, -run, 0f, z => Math.Max(1f, Math.Min(roof + 1f, site.Ground(beside, z) + 1f)), part);
            }
        }

        static void Railing(TunnelMesh mesh, float half, float y, float z)
        {
            mesh.Box(TunnelPart.Steel, new Vector3(-half, y + 1f, z), new Vector3(half, y + 1.08f, z + 0.08f), under: true);
            for (float x = -half; x <= half + 0.01f; x += 2f) mesh.Box(TunnelPart.Steel, new Vector3(x - 0.04f, y, z), new Vector3(x + 0.04f, y + 1f, z + 0.08f));
        }

        /// <summary>How far daylight screens reach before the mouth, metres.</summary>
        public const float ScreensLength = 30f;

        /// <summary>Beams across the road on side walls, closer together towards the mouth, so the light falls off step by step.</summary>
        static void Screens(TunnelMesh mesh, float half, float crown)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side < 0 ? -half - 0.4f : half;
                mesh.Box(TunnelPart.Concrete, new Vector3(x, Bottom, -ScreensLength), new Vector3(x + 0.4f, 1.1f, 0f));
                mesh.Box(TunnelPart.Concrete, new Vector3(x, crown - 0.5f, -ScreensLength), new Vector3(x + 0.4f, crown, 0f), under: true);
            }

            float z = 0f, gap = 0.8f;
            while (z - gap > -ScreensLength)
            {
                z -= gap;
                mesh.Box(TunnelPart.Steel, new Vector3(-half, crown - 0.5f, z - 0.35f), new Vector3(half, crown, z), under: true);
                gap *= 1.12f;
            }

            for (float p = -ScreensLength; p < -0.5f; p += 5f)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side < 0 ? -half - 0.4f : half;
                    mesh.Box(TunnelPart.Concrete, new Vector3(x, 1.1f, p), new Vector3(x + 0.4f, crown - 0.5f, p + 0.5f));
                }
            }
        }

        static void Hoods(TunnelMesh mesh, EntranceSite site, float half, float top)
        {
            float hood = Math.Max(5f, site.Hood);
            Wall(mesh, site, TunnelPart.Concrete, WallHalf(site, half * HoodWider, top), top, WallThickness);
            for (int i = 0; i < site.Openings.Count; i++)
            {
                EntranceOpening o = site.Openings[i];
                BoreOutline wide = HoodOutline(site, i);
                // A small bore beside the others (a service bore) has no trains and no hood.
                if (o.Outline.HalfWidth < 0.6f * Widest(site)) continue;
                float thick = Math.Max(0.35f, o.Lining);
                Tube(mesh, TunnelPart.Concrete, o, wide, thick, y => -hood, 0f);
                if (site.Kind != TunnelPortalKind.VentedHood) continue;
                // Vents along both sides, wider apart towards the open end.
                float y0 = o.Y + Math.Max(1.5f, wide.SpringTop - 0.6f), gap = 6f;
                for (float z = -4f; z - 2.5f > -hood; z -= 2.5f + gap, gap *= 1.15f)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = o.X + side * (wide.HalfWidthAt(y0 - o.Y) + thick + 0.05f);
                        mesh.Quad(TunnelPart.Dark, new Vector3(x, y0 - 0.6f, z - 2.5f), new Vector3(x, y0 - 0.6f, z), new Vector3(x, y0 + 0.6f, z), new Vector3(x, y0 + 0.6f, z - 2.5f), Vector3.UnitX * side);
                    }
                }
            }
        }

        static float Widest(EntranceSite site)
        {
            float widest = 0f;
            foreach (EntranceOpening o in site.Openings) widest = Math.Max(widest, o.Outline.HalfWidth);
            return widest;
        }

        /// <summary>A bore's hood: wider than the bore, but never into its neighbour's.</summary>
        public static BoreOutline HoodOutline(EntranceSite site, int index)
        {
            EntranceOpening o = site.Openings[index];
            float grow = o.Outline.HalfWidth * (HoodWider - 1f);
            for (int k = 0; k < site.Openings.Count; k++)
            {
                if (k == index) continue;
                float room = Math.Abs(site.Openings[k].X - o.X) - o.Outline.HalfWidth - site.Openings[k].Outline.HalfWidth;
                grow = Math.Min(grow, room * 0.5f - Math.Max(0.35f, o.Lining));
            }

            return grow > 0.02f ? o.Outline.Grown(grow) : o.Outline;
        }

        /// <summary>
        /// Earth over the first metres of the bores, where the approach's cutting left the ground lower than their crown.
        /// Its surface dips under the ground wherever that is higher, so it needs no edge of its own. A sloped entrance's
        /// comes down with its lining's cut, a cliff's nearly upright (so steep that the ground's own colours make it rock);
        /// the others' stops behind their wall.
        /// </summary>
        static void Earth(TunnelMesh mesh, EntranceSite site, float half, float crown)
        {
            bool sloped = site.Kind == TunnelPortalKind.Sloped;
            bool cliff = site.Kind == TunnelPortalKind.CliffFace, walled = !sloped && !cliff;
            float cover = crown + (walled ? Math.Min(0.5f, Parapet - 0.3f) : 0.3f), flat = half + EarthShoulder, reach = flat + 1.5f * (cover + 1f);
            if (site.Kind == TunnelPortalKind.OpenBox || site.Kind == TunnelPortalKind.StreetRamp) cover = crown + 0.2f;
            float from = sloped ? -(crown * SlopedRun) : walled ? 0.5f : -cover * CliffRun, to = Math.Max(from + 2f, 4f);
            while (to < 80f && !(Over(site, half, to, cover) && Over(site, half, to + 3f, cover))) to += 2f;

            float Height(float x, float z)
            {
                float top = cover - Math.Max(0f, Math.Abs(x) - flat) / 1.5f;
                if (z < 0f && !walled) top = Math.Min(top, cover + z / (cliff ? CliffRun : SlopedRun));
                float ground = site.Ground(x, z);
                // Far enough under the ground, where that covers it, never to show through.
                return top > ground + 0.02f ? top : ground - 0.4f;
            }

            int nx = (int)Math.Ceiling(2f * reach / 1.5f), nz = (int)Math.Ceiling((to - from) / 1f);
            var rows = new Vector3[nz + 1, nx + 1];
            for (int j = 0; j <= nz; j++)
            {
                for (int i = 0; i <= nx; i++)
                {
                    float x = -reach + 2f * reach * i / nx, z = from + (to - from) * j / nz;
                    rows[j, i] = new Vector3(x, Height(x, z), z);
                }
            }

            for (int j = 0; j < nz; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    Vector3 a = rows[j, i], b = rows[j, i + 1], c = rows[j + 1, i + 1], d = rows[j + 1, i];
                    if (Under(site, a) && Under(site, b) && Under(site, c) && Under(site, d)) continue;
                    Up(mesh, a, b, c);
                    Up(mesh, a, c, d);
                }
            }
        }

        static bool Over(EntranceSite site, float half, float z, float cover) =>
            site.Ground(0f, z) >= cover && site.Ground(-half, z) >= cover && site.Ground(half, z) >= cover;

        static bool Under(EntranceSite site, Vector3 p) => p.Y < site.Ground(p.X, p.Z);

        static void Up(TunnelMesh mesh, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.LengthSquared() < 1e-10f) return;
            n = Vector3.Normalize(n);
            mesh.Triangle(TunnelPart.Earth, a, b, c, n.Y < 0f ? -n : n);
        }
    }
}
