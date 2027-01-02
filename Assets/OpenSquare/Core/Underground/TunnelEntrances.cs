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

        /// <summary>Its floor over its running surface, usually a little under it.</summary>
        public float Floor;

        /// <summary>A second deck in it: its underside and surface, above the bore's running surface; 0 for none.</summary>
        public float DeckUnder, DeckTop;

        /// <summary>How steeply the bore climbs from the mouth inwards, metres for a metre; negative where it goes down. A funicular's may be 0.5.</summary>
        public float Rise;

        /// <summary>How much higher the bore is at <paramref name="z"/> behind the entrance's plane than at its mouth.</summary>
        public readonly float RiseAt(float z) => Rise * Math.Max(0f, z - Math.Max(0f, Set));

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

        /// <summary>The running surface's middle from the mouth outwards, in the entrance's frame, and half its width with its edges; empty for straight out.</summary>
        public readonly List<Vector3> Approach = new List<Vector3>();
        public float ApproachHalf;

        /// <summary>The line goes straight into the hillside (#1763): no cutting before the mouth, the bores' first metres under earth laid over them.</summary>
        public bool Straight;

        /// <summary>A vacuum tube passes here: each bore has a steel seal round it, whatever the entrance (#1763).</summary>
        public bool Sealed;

        /// <summary>What is being built here now (<see cref="TunnelPortalKind.Auto"/>: nothing), and a new hood's length.</summary>
        public TunnelPortalKind Building;
        public float BuildingHood;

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

        /// <summary>The foot of walls: under the running surface, or under the lowest bore's floor where that is lower (a canal's, a suspended monorail's).</summary>
        static float Bottom(EntranceSite site)
        {
            float low = 0f;
            foreach (EntranceOpening o in site.Openings) low = Math.Min(low, o.Y + o.Floor);
            return low - 0.8f;
        }

        const int Arc = 14;

        /// <summary>Width of a hood against its bore's: 1.4 times the area, as the Shinkansen's hoods have.</summary>
        public const float HoodWider = 1.18f;

        public static void Build(EntranceSite site, TunnelMesh mesh)
        {
            if (site.Openings.Count == 0) return;
            float half = Half(site), crown = Crown(site);
            float behind = Math.Max(site.Ground(0f, 6f), Math.Max(site.Ground(-half, 6f), site.Ground(half, 6f)));
            // The wall holds back the ground behind it, as far up as the opening is high and no more than 6 m: a foot tunnel's stays small.
            float top = Math.Max(crown + Parapet, Math.Min(behind + 0.5f, crown + Math.Min(6f, Math.Max(2f, crown))));
            switch (site.Kind)
            {
                case TunnelPortalKind.Sloped:
                    foreach (EntranceOpening o in site.Openings)
                    {
                        float drop = SlopedDrop(site), run = SlopeRun(o) + drop * SlopedRun;
                        Tube(mesh, TunnelPart.Concrete, o, o.Outline, o.Lining, y => -Math.Max(0f, o.Outline.Roof - y) * SlopedRun, 8f, Own(site, o));
                        // A low kerb on each side where the lining's foot runs out.
                        Side(mesh, site, o.X - o.Outline.HalfWidth - o.Lining - 0.3f, 0.3f, -run - 1f, -run * 0.6f, z => 0.4f - drop, TunnelPart.Concrete);
                        Side(mesh, site, o.X + o.Outline.HalfWidth + o.Lining, 0.3f, -run - 1f, -run * 0.6f, z => 0.4f - drop, TunnelPart.Concrete);
                    }

                    break;

                case TunnelPortalKind.CliffFace:
                    foreach (EntranceOpening o in site.Openings) Tube(mesh, TunnelPart.Concrete, o, o.Outline, Math.Max(o.Lining, 0.5f), y => -2f, 10f, Own(site, o));
                    break;

                case TunnelPortalKind.OpenBox:
                    Wall(mesh, site, TunnelPart.Concrete, Beside(site, half) + SideWall, crown + 0.8f, WallThickness);
                    // The roof slab's edge stands out over the mouth, with a railing on it.
                    mesh.Box(TunnelPart.Concrete, new Vector3(-half, crown + 0.1f, -0.6f), new Vector3(half, crown + 0.8f, 0f), under: true);
                    Railing(mesh, half, crown + 0.8f, -0.45f);
                    SideWalls(mesh, site, half, 14f, crown + 0.8f);
                    break;

                case TunnelPortalKind.StreetRamp:
                    Wall(mesh, site, TunnelPart.Concrete, Beside(site, half) + SideWall, crown + 0.5f, 0.6f);
                    Railing(mesh, half, crown + 0.5f, 0.3f);
                    SideWalls(mesh, site, half, 45f, crown + 0.5f);
                    break;

                case TunnelPortalKind.DaylightScreens:
                    Wall(mesh, site, TunnelPart.Concrete, WallHalf(site, half, top), top, WallThickness);
                    Screens(mesh, site, half, crown);
                    break;

                case TunnelPortalKind.Hood:
                case TunnelPortalKind.VentedHood:
                    Hoods(mesh, site, half, top);
                    break;

                case TunnelPortalKind.Arch:
                {
                    float wall = WallHalf(site, half, top);
                    Wall(mesh, site, TunnelPart.Stone, wall, top, WallThickness);
                    foreach (EntranceOpening o in site.Openings) Tube(mesh, TunnelPart.Stone, o, o.Outline, 0.6f, y => -0.25f, 0.1f, Own(site, o));
                    // The coping.
                    mesh.Box(TunnelPart.Stone, new Vector3(-wall - 0.2f, top, -0.3f), new Vector3(wall + 0.2f, top + 0.3f, WallThickness + 0.2f), under: true);
                    break;
                }

                case TunnelPortalKind.TubeCollar:
                    Wall(mesh, site, TunnelPart.Concrete, WallHalf(site, half, top), top, WallThickness);
                    foreach (EntranceOpening o in site.Openings)
                    {
                        Tube(mesh, TunnelPart.Concrete, o, o.Outline, o.Lining, y => -3f, 0.1f, Own(site, o));
                        Seal(mesh, site, o, 0f);
                    }

                    break;

                default:
                    Wall(mesh, site, TunnelPart.Concrete, WallHalf(site, half, top), top, WallThickness);
                    if (!site.Straight) Wings(mesh, site, Math.Max(half, site.ClearHalf + 0.3f), top);
                    break;
            }

            if (site.Straight && Walled(site.Kind)) Shoulders(mesh, site, half, crown, top);
            if (site.Sealed && site.Kind != TunnelPortalKind.TubeCollar)
            {
                foreach (EntranceOpening o in site.Openings) Seal(mesh, site, o, site.Kind == TunnelPortalKind.Sloped ? -SlopeRun(o) * 0.5f : site.Kind == TunnelPortalKind.CliffFace ? -2f : 0f);
            }

            foreach (EntranceOpening o in site.Openings)
            {
                // Where the ground over a mouth is thin, the lining's outside shows until the earth closes over it.
                Tube(mesh, TunnelPart.Concrete, o, o.Outline, o.Lining, y => 0.5f, 12f + o.Set, Own(site, o), outsideOnly: true);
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
            if (site.Building != TunnelPortalKind.Auto) Works(mesh, site, Math.Max(half, site.ClearHalf + 0.3f), crown);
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

        /// <summary>
        /// How far to each side a bore's lining may be drawn: to the middle of the wall between it and the bore beside it. The
        /// bores of a road with a narrow median have a wall between them thinner than a lining, and the outside of one's
        /// would stand in the other, beside its traffic (#1763).
        /// </summary>
        static (float Left, float Right) Own(EntranceSite site, in EntranceOpening o)
        {
            float left = float.NegativeInfinity, right = float.PositiveInfinity;
            foreach (EntranceOpening n in site.Openings)
            {
                if (n.X > o.X && n.Left > o.X) right = Math.Min(right, Math.Max(o.Right, (o.Right + n.Left) * 0.5f));
                else if (n.X < o.X && n.Right < o.X) left = Math.Max(left, Math.Min(o.Left, (o.Left + n.Right) * 0.5f));
            }

            return (left, right);
        }

        /// <summary>How high the earth lies over a crown that no wall holds it back from.</summary>
        const float OpenCover = 0.3f;

        /// <summary>Where the earth over a sloped entrance comes down to the ground beside the way in, metres before the mouth.</summary>
        static float SlopedFoot(EntranceSite site) => (Crown(site) + OpenCover + SlopedDrop(site)) * SlopedRun;

        /// <summary>
        /// How far under the running surface the ground beside a sloped entrance lies, where a bore reaches well below that (a
        /// monorail's, its beam or its hanging train over the ground): the earth goes on down to it, or its edge hangs in the air (#1763).
        /// </summary>
        static float SlopedDrop(EntranceSite site)
        {
            float deep = 0f;
            foreach (EntranceOpening o in site.Openings) deep = Math.Max(deep, -(o.Y + o.Floor));
            if (deep < DeepFloor) return 0f;
            float x = Half(site) + 0.5f, z = -(Crown(site) + OpenCover) * SlopedRun;
            return Math.Clamp(-Math.Min(site.Ground(-x, z), site.Ground(x, z)), 0f, deep);
        }

        /// <summary>From how far under the running surface a bore's floor lies well below it.</summary>
        const float DeepFloor = 0.5f;

        static float SlopeRun(in EntranceOpening o) => Math.Max(0f, o.Outline.Roof) * SlopedRun;

        /// <summary>The ground is cut from this far above the running surface up, where the bore's floor is near it.</summary>
        public const float CutFloor = 0.03f;

        /// <summary>From how far above the running surface the ground is cut: from the bore's floor where that lies well below (water, a hanging train).</summary>
        public static float CutFrom(float floorLevel, BoreOutline outline)
        {
            float floor = Math.Max(floorLevel, outline.Floor);
            return floor < -DeepFloor ? floor + 0.18f : CutFloor;
        }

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
                    // The earth over the lining comes down a little before the lining's own foot: open to there, or its edge lies across the road.
                    TunnelPortalKind.Sloped => -SlopedFoot(site) - 0.1f,
                    TunnelPortalKind.CliffFace => -2f,
                    TunnelPortalKind.TubeCollar => -3f,
                    TunnelPortalKind.Hood or TunnelPortalKind.VentedHood => -Math.Max(5f, site.Hood),
                    _ => -0.2f,
                };
                // The hill's foot may reach over the road a little before the mouth: open as far as it does.
                while (from > -FootReach && FootOver(site, o, from)) from -= 0.25f;
                cuts.Add(new EntranceCut { Opening = grown, From = from, To = to + 4f });
            }

            return cuts;
        }

        /// <summary>How far before a mouth the hill's foot is cut off the road, at most, metres.</summary>
        const float FootReach = 6f;

        /// <summary>Whether the ground lies over the road before the mouth: by its middle, for beside it a cutting's slope may well be higher.</summary>
        static bool FootOver(EntranceSite site, in EntranceOpening o, float z)
        {
            float side = o.Outline.HalfWidth * 0.5f, over = o.Y + CutFloor;
            return site.Ground(o.X, z) > over || site.Ground(o.X - side, z) > over || site.Ground(o.X + side, z) > over;
        }

        static bool Covered(EntranceSite site, in EntranceOpening o, float z)
        {
            float side = o.Outline.HalfWidth;
            for (int i = 0; i < 3; i++)
            {
                float crown = o.Crown + o.RiseAt(z + i * 2f) + o.Lining + 0.3f;
                if (site.Ground(o.X, z + i * 2f) < crown || site.Ground(o.X - side, z + i * 2f) < crown || site.Ground(o.X + side, z + i * 2f) < crown) return false;
            }

            return true;
        }

        // ---- Parts ------------------------------------------------------------------

        /// <summary>A wall across the mouth with the bores' openings left out, whatever their outlines.</summary>
        static void Wall(TunnelMesh mesh, EntranceSite site, TunnelPart part, float half, float top, float thick)
        {
            float low = Bottom(site);
            Face(mesh, part, site.Openings, -half, half, low, top, 0f, -Vector3.UnitZ);
            Face(mesh, part, site.Openings, -half, half, low, top, thick, Vector3.UnitZ);
            mesh.Quad(part, new Vector3(-half, top, 0f), new Vector3(half, top, 0f), new Vector3(half, top, thick), new Vector3(-half, top, thick), Vector3.UnitY);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = half * side;
                mesh.Quad(part, new Vector3(x, low, 0f), new Vector3(x, low, thick), new Vector3(x, top, thick), new Vector3(x, top, 0f), Vector3.UnitX * side);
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
        /// <paramref name="back"/>: outside, inside up to the mouth, and the rim between them. Its outside keeps within <paramref name="own"/> (<see cref="Own"/>).
        /// </summary>
        static void Tube(TunnelMesh mesh, TunnelPart part, EntranceOpening o, BoreOutline inner, float thick, Func<float, float> front, float back, (float Left, float Right) own, bool outsideOnly = false)
        {
            List<Vector2> a = inner.Ring(Arc), b = inner.Grown(thick).Ring(Arc);
            for (int i = 0; i < b.Count; i++) b[i] = new Vector2(Math.Max(own.Left - o.X, Math.Min(own.Right - o.X, b[i].X)), b[i].Y);
            for (int i = 0; i < a.Count; i++)
            {
                int j = (i + 1) % a.Count;
                Vector2 a0 = a[i], a1 = a[j], b0 = b[i], b1 = b[j];
                Vector2 edge = b1 - b0;
                if (edge.LengthSquared() < 1e-8f) continue;
                Vector2 n2 = Vector2.Normalize(new Vector2(edge.Y, -edge.X));   // outwards of a counter-clockwise ring
                var n = new Vector3(n2.X, n2.Y, 0f);
                Vector3 P(Vector2 p, float z) => new Vector3(o.X + p.X, o.Y + p.Y + o.RiseAt(z), z);
                float f0 = front(a0.Y), f1 = front(a1.Y), mouth = Math.Max(0f, o.Set);
                // Level before the bore's mouth, and behind it up or down with the bore: level there too, it would hang in a steep one.
                if (o.Rise != 0f && back > mouth && (f0 < mouth || f1 < mouth))
                {
                    float m0 = Math.Max(f0, mouth), m1 = Math.Max(f1, mouth);
                    mesh.Quad(part, P(b0, f0), P(b1, f1), P(b1, m1), P(b0, m0), n);
                    mesh.Quad(part, P(b0, m0), P(b1, m1), P(b1, back), P(b0, back), n);
                }
                else mesh.Quad(part, P(b0, f0), P(b1, f1), P(b1, back), P(b0, back), n);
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

        /// <summary>The steel flange that seals a vacuum tube at its mouth, <paramref name="at"/> its plane.</summary>
        static void Seal(TunnelMesh mesh, EntranceSite site, in EntranceOpening o, float at) =>
            Tube(mesh, TunnelPart.Steel, o, o.Outline.Grown(o.Lining), 0.25f, y => at - 0.8f, at + 0.1f, Own(site, o));

        /// <summary>Whether a kind has a wall across the mouth that holds the earth over the bores.</summary>
        static bool Walled(TunnelPortalKind kind) => kind != TunnelPortalKind.Sloped && kind != TunnelPortalKind.CliffFace;

        /// <summary>
        /// The wall going on to both sides of a mouth that stands out of the hillside (#1763), falling with the earth laid over the bores
        /// until that meets the ground: the earth has no open edge, and the wall no more height than it holds.
        /// </summary>
        static void Shoulders(TunnelMesh mesh, EntranceSite site, float half, float crown, float top)
        {
            const float Piece = 1f, Over = 0.4f;
            TunnelPart part = site.Kind == TunnelPortalKind.Arch ? TunnelPart.Stone : TunnelPart.Concrete;
            float wall = site.Kind == TunnelPortalKind.OpenBox || site.Kind == TunnelPortalKind.StreetRamp ? Beside(site, half) + SideWall
                : WallHalf(site, site.Kind == TunnelPortalKind.Hood || site.Kind == TunnelPortalKind.VentedHood ? half * HoodWider : half, top);
            float low = Bottom(site), cover = EarthCover(site.Kind, crown), flat = half + EarthShoulder;
            float At(float x) => Math.Min(top, cover - Math.Max(0f, x - flat) / 1.5f + Over);
            for (int side = -1; side <= 1; side += 2)
            {
                for (float x = wall; x < wall + 40f; x += Piece)
                {
                    float x1 = x + Piece, t0 = At(x), t1 = At(x1), a = x * side, b = x1 * side;
                    // Down to where the ground, before the wall or behind it, is as high.
                    if (t0 <= Math.Max(site.Ground(a, -0.3f), site.Ground(a, WallThickness)) + 0.05f) break;
                    mesh.Quad(part, new Vector3(a, low, 0f), new Vector3(b, low, 0f), new Vector3(b, t1, 0f), new Vector3(a, t0, 0f), -Vector3.UnitZ);
                    mesh.Quad(part, new Vector3(a, low, WallThickness), new Vector3(b, low, WallThickness), new Vector3(b, t1, WallThickness), new Vector3(a, t0, WallThickness), Vector3.UnitZ);
                    mesh.Quad(part, new Vector3(a, t0, 0f), new Vector3(b, t1, 0f), new Vector3(b, t1, WallThickness), new Vector3(a, t0, WallThickness), Vector3.Normalize(new Vector3(side * (t0 - t1), Piece, 0f)));
                }
            }
        }

        /// <summary>How far a headwall runs to each side: until the cutting's slope before it is as high as it is.</summary>
        static float WallHalf(EntranceSite site, float half, float top)
        {
            float wall = Math.Max(half + 1f, site.ClearHalf + 1f);
            if (site.Straight) return wall;   // no cutting's slope to reach: its shoulders go on with the earth (#1763)
            while (wall < half + 14f && Math.Min(site.Ground(-wall, -0.5f), site.Ground(wall, -0.5f)) < top - 0.5f
                && Math.Max(site.Ground(-wall, 4f), site.Ground(wall, 4f)) > 1f) wall += 1f;
            return wall;
        }

        /// <summary>A wall along the approach, <paramref name="x"/> its left face, from z <paramref name="from"/> to <paramref name="to"/>, its top given along it.</summary>
        static void Side(TunnelMesh mesh, EntranceSite site, float x, float thick, float from, float to, Func<float, float> top, TunnelPart part)
        {
            const float Step = 3f;
            float low = Bottom(site);
            int n = Math.Max(1, (int)Math.Ceiling((to - from) / Step));
            for (int i = 0; i < n; i++)
            {
                float z0 = from + (to - from) * i / n, z1 = from + (to - from) * (i + 1) / n, t0 = top(z0), t1 = top(z1);
                Vector3 P(float px, float y, float z) => new Vector3(px, y, z);
                float x1 = x + thick;
                mesh.Quad(part, P(x, low, z0), P(x, low, z1), P(x, t1, z1), P(x, t0, z0), -Vector3.UnitX);
                mesh.Quad(part, P(x1, low, z0), P(x1, low, z1), P(x1, t1, z1), P(x1, t0, z0), Vector3.UnitX);
                Vector3 up = Vector3.Normalize(new Vector3(0f, z1 - z0, t0 - t1));
                mesh.Quad(part, P(x, t0, z0), P(x1, t0, z0), P(x1, t1, z1), P(x, t1, z1), up);
                if (i == 0) mesh.Quad(part, P(x, low, z0), P(x1, low, z0), P(x1, t0, z0), P(x, t0, z0), -Vector3.UnitZ);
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

        /// <summary>The walls along a cutting: their thickness, how far they stand over the ground beside them, and from which depth they are needed, metres.</summary>
        const float SideWall = 0.5f, SideParapet = 1f, SideFrom = 0.5f;

        /// <summary>Where the walls along the approach stand, from its middle: outside the bores and outside the road with its edges.</summary>
        static float Beside(EntranceSite site, float half)
        {
            float off = site.Approach.Count > 1 ? Math.Abs(site.Approach[0].X) : 0f;
            return Math.Max(half + off, Math.Max(site.ClearHalf, site.ApproachHalf) + 0.3f);
        }

        /// <summary>
        /// Walls along both sides of the approach for as long as it lies in a cutting: from under the road to a metre over the
        /// ground as it is beyond the cutting's slope, and earth between the wall and that ground. Never far over the entrance's roof.
        /// </summary>
        static void SideWalls(TunnelMesh mesh, EntranceSite site, float half, float longest, float roof)
        {
            var path = new List<Vector3>();
            if (site.Approach.Count > 1) Even(site.Approach, 3f, path);
            else Even(new List<Vector3> { Vector3.Zero, new Vector3(0f, 0f, -longest) }, 3f, path);
            float at = Beside(site, half), low = Bottom(site);
            for (int side = -1; side <= 1; side += 2)
            {
                var stations = new List<Station>();
                for (int i = 0; i < path.Count; i++)
                {
                    Vector3 d = path[Math.Min(path.Count - 1, i + 1)] - path[Math.Max(0, i - 1)];
                    float length = (float)Math.Sqrt(d.X * d.X + d.Z * d.Z);
                    if (length < 1e-3f) continue;
                    var st = new Station { At = path[i], Out = new Vector3(-d.Z / length, 0f, d.X / length) * side };
                    float natural = Natural(site, st, at), rise = natural - path[i].Y;
                    bool last = i == path.Count - 1 || i > 1 && rise < SideFrom;
                    st.Level = Math.Min(natural, path[i].Y + roof);
                    // It comes down to the ground at its end.
                    if (last) st.Level = Math.Min(st.Level, site.Ground(st.X(at + SideWall), st.Z(at + SideWall)));
                    st.Top = Math.Max(path[i].Y + SideParapet, st.Level + SideParapet);
                    st.Reach = at + SideWall;
                    while (st.Reach < at + 30f && site.Ground(st.X(st.Reach), st.Z(st.Reach)) < st.Level) st.Reach += 0.5f;
                    stations.Add(st);
                    if (last) break;
                }

                for (int i = 1; i < stations.Count; i++)
                {
                    Station a = stations[i - 1], b = stations[i];
                    float la = a.At.Y + low, lb = b.At.Y + low, outer = at + SideWall;
                    mesh.Quad(TunnelPart.Concrete, a.P(at, la), b.P(at, lb), b.P(at, b.Top), a.P(at, a.Top), -a.Out);
                    mesh.Quad(TunnelPart.Concrete, a.P(outer, la), b.P(outer, lb), b.P(outer, b.Top), a.P(outer, a.Top), a.Out);
                    mesh.Quad(TunnelPart.Concrete, a.P(at, a.Top), b.P(at, b.Top), b.P(outer, b.Top), a.P(outer, a.Top), Vector3.UnitY);
                    if (i == stations.Count - 1) mesh.Quad(TunnelPart.Concrete, b.P(at, lb), b.P(outer, lb), b.P(outer, b.Top), b.P(at, b.Top), Vector3.Normalize(b.At - a.At));
                    if (a.Reach <= outer + 0.01f && b.Reach <= outer + 0.01f) continue;
                    // The fill begins a little behind the entrance's plane, under the earth over the bores.
                    Station f = a;
                    if (i == 1) f.At += Vector3.Normalize(a.At - b.At) * 0.8f;
                    Vector3 fa = f.P(outer, a.Level), fb = b.P(outer, b.Level), ra = f.P(a.Reach, a.Level), rb = b.P(b.Reach, b.Level);
                    Vector3 sa = f.P(a.Reach + 1f, 0f), sb = b.P(b.Reach + 1f, 0f);
                    sa.Y = Math.Min(a.Level, site.Ground(sa.X, sa.Z)) - 0.4f;
                    sb.Y = Math.Min(b.Level, site.Ground(sb.X, sb.Z)) - 0.4f;
                    Up(mesh, fa, fb, rb);
                    Up(mesh, fa, rb, ra);
                    Up(mesh, ra, rb, sb);
                    Up(mesh, ra, sb, sa);
                }
            }
        }

        /// <summary>A cross-section of the approach on one side: the road there, the level way out from it, the earth's level behind the wall, the wall's top and where the ground reaches that level.</summary>
        struct Station
        {
            public Vector3 At, Out;
            public float Level, Top, Reach;
            public readonly float X(float across) => At.X + Out.X * across;
            public readonly float Z(float across) => At.Z + Out.Z * across;
            public readonly Vector3 P(float across, float y) => new Vector3(X(across), y, Z(across));
        }

        /// <summary>The ground's height beyond the cutting's slope.</summary>
        static float Natural(EntranceSite site, in Station st, float from)
        {
            const float Step = 1f, Steep = 0.35f;
            bool slope = false;
            float height = site.Ground(st.X(from), st.Z(from));
            for (float a = from + Step; a < from + 30f; a += Step)
            {
                float next = site.Ground(st.X(a), st.Z(a));
                bool steep = next - height > Steep * Step;
                if (slope && !steep || !slope && a > from + 4f) return Math.Max(height, next);
                slope |= steep;
                height = next;
            }

            return height;
        }

        /// <summary>The same line with points every <paramref name="step"/> metres.</summary>
        static void Even(List<Vector3> line, float step, List<Vector3> into)
        {
            into.Add(line[0]);
            for (int i = 1; i < line.Count; i++)
            {
                int n = Math.Max(1, (int)Math.Ceiling(Vector3.Distance(line[i - 1], line[i]) / step));
                for (int k = 1; k <= n; k++) into.Add(Vector3.Lerp(line[i - 1], line[i], k / (float)n));
            }
        }

        /// <summary>An entrance being built: a scaffolding tower on each side of the mouth, and for a hood its ribs, over the running traffic.</summary>
        static void Works(TunnelMesh mesh, EntranceSite site, float half, float crown)
        {
            const float Pole = 0.06f, Bay = 2.4f, Deep = 1.4f, Lift = 2f;
            int lifts = Math.Max(2, (int)Math.Ceiling((crown + 1f) / Lift));
            for (int side = -1; side <= 1; side += 2)
            {
                float x0 = side < 0 ? -half - 0.4f - Deep : half + 0.4f, x1 = x0 + Deep;
                const float Z0 = -0.6f - Bay, Z1 = -0.6f;
                foreach (float x in new[] { x0, x1 })
                {
                    foreach (float z in new[] { Z0, Z1 }) mesh.Box(TunnelPart.Steel, new Vector3(x - Pole, -0.5f, z - Pole), new Vector3(x + Pole, lifts * Lift + 1f, z + Pole));
                    for (int i = 1; i <= lifts; i++) mesh.Box(TunnelPart.Steel, new Vector3(x - Pole, i * Lift + 0.9f, Z0), new Vector3(x + Pole, i * Lift + 1f, Z1), under: true);
                }

                for (int i = 1; i <= lifts; i++) mesh.Box(TunnelPart.Steel, new Vector3(x0, i * Lift - 0.06f, Z0), new Vector3(x1, i * Lift, Z1), under: true);
            }

            if (site.Building != TunnelPortalKind.Hood && site.Building != TunnelPortalKind.VentedHood) return;
            float hood = Math.Max(5f, site.BuildingHood);
            for (int i = 0; i < site.Openings.Count; i++)
            {
                EntranceOpening o = site.Openings[i];
                if (o.Outline.HalfWidth < 0.6f * Widest(site)) continue;
                for (float z = 4f; z <= hood + 0.01f; z += 4f) Rib(mesh, o, HoodOutline(site, i), -z);
            }
        }

        /// <summary>A steel rib round an outline, above the ground.</summary>
        static void Rib(TunnelMesh mesh, in EntranceOpening o, BoreOutline inner, float z)
        {
            const float Thick = 0.25f, Wide = 0.3f;
            List<Vector2> a = inner.Ring(Arc), b = inner.Grown(Thick).Ring(Arc);
            float x = o.X, y = o.Y;
            Vector3 P(Vector2 p, float at) => new Vector3(x + p.X, y + p.Y, at);
            for (int i = 0; i < a.Count; i++)
            {
                int j = (i + 1) % a.Count;
                Vector2 edge = b[j] - b[i];
                if (edge.LengthSquared() < 1e-8f || Math.Max(a[i].Y, a[j].Y) <= inner.Floor + 0.01f) continue;
                Vector2 n = Vector2.Normalize(new Vector2(edge.Y, -edge.X));
                var way = new Vector3(n.X, n.Y, 0f);
                mesh.Quad(TunnelPart.Steel, P(b[i], z), P(b[j], z), P(b[j], z + Wide), P(b[i], z + Wide), way);
                mesh.Quad(TunnelPart.Steel, P(a[i], z), P(a[j], z), P(a[j], z + Wide), P(a[i], z + Wide), -way);
                mesh.Quad(TunnelPart.Steel, P(a[i], z), P(a[j], z), P(b[j], z), P(b[i], z), -Vector3.UnitZ);
                mesh.Quad(TunnelPart.Steel, P(a[i], z + Wide), P(a[j], z + Wide), P(b[j], z + Wide), P(b[i], z + Wide), Vector3.UnitZ);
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
        static void Screens(TunnelMesh mesh, EntranceSite site, float half, float crown)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side < 0 ? -half - 0.4f : half;
                mesh.Box(TunnelPart.Concrete, new Vector3(x, Bottom(site), -ScreensLength), new Vector3(x + 0.4f, 1.1f, 0f));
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
                Tube(mesh, TunnelPart.Concrete, o, wide, thick, y => -hood, 0f, Own(site, o));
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
            bool cliff = site.Kind == TunnelPortalKind.CliffFace, walled = Walled(site.Kind);
            float cover = EarthCover(site.Kind, crown), flat = half + EarthShoulder, reach = flat + 1.5f * (cover + 1f + (sloped ? SlopedDrop(site) : 0f));
            float from = sloped ? -SlopedFoot(site) : walled ? 0.5f : -cover * CliffRun, to = Math.Max(from + 2f, 4f);
            while (to < 80f && !(Over(site, half, to, cover) && Over(site, half, to + 3f, cover))) to += 2f;
            // And on under the ground there: seen from a distance that is drawn coarser, and lower beside a cutting (TerrainLevelFloor).
            float covered = to;
            to += CoarserGround;

            float Height(float x, float z)
            {
                float top = cover + Climb(site, z) - Math.Max(0f, Math.Abs(x) - flat) / 1.5f;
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
                    bool under = Under(site, a) && Under(site, b) && Under(site, c) && Under(site, d);
                    if (under && (a.Z < covered - 0.5f || Math.Min(Math.Abs(a.X), Math.Abs(b.X)) > half)) continue;
                    Up(mesh, a, b, c);
                    Up(mesh, a, c, d);
                }
            }
        }

        /// <summary>How much further than the ground itself needs the earth goes on over the bores, metres: two samples of the ground as it is drawn from as far as a mouth is open.</summary>
        const float CoarserGround = 8f;

        /// <summary>How high the earth lies over the bores' first metres.</summary>
        static float EarthCover(TunnelPortalKind kind, float crown) =>
            crown + (kind == TunnelPortalKind.OpenBox || kind == TunnelPortalKind.StreetRamp ? 0.2f : Walled(kind) ? Math.Min(0.5f, Parapet - 0.3f) : OpenCover);

        static bool Over(EntranceSite site, float half, float z, float cover)
        {
            cover += Climb(site, z);
            return site.Ground(0f, z) >= cover && site.Ground(-half, z) >= cover && site.Ground(half, z) >= cover;
        }

        /// <summary>How much higher the earth over the bores lies at <paramref name="z"/> than at the mouth: as the one that climbs most, or goes down least.</summary>
        static float Climb(EntranceSite site, float z)
        {
            float most = float.NegativeInfinity;
            foreach (EntranceOpening o in site.Openings) most = Math.Max(most, o.RiseAt(z));
            return most;
        }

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
